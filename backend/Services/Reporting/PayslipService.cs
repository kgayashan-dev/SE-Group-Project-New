using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using backend.Reports.Models;
using Microsoft.Extensions.Logging;

namespace backend.Services.Reporting;

// Provides the payslip business operations used by the application.
public class PayslipService : IPayslipService
{
    private readonly DBAccess _dba;
    private readonly ILogger<PayslipService> _logger;

    public PayslipService(DBAccess dba, ILogger<PayslipService> logger)
    {
        _dba = dba;
        _logger = logger;
    }

    // Returns the result produced by get payslip data.
    public async Task<PayslipReportModel?> GetPayslipDataAsync(long payrollRecordId, string requestedBy)
    {
        if (string.IsNullOrWhiteSpace(requestedBy))
            throw new ArgumentException("Authenticated user identity is required for payslip generation.", nameof(requestedBy));

        return await Task.Run(() =>
        {
            var parameters = new[]
            {
                new SqlParameter("@PayrollRecordID", SqlDbType.BigInt) { Value = payrollRecordId },
                new SqlParameter("@RequestedBy", SqlDbType.NVarChar, 100) { Value = requestedBy.Trim() }
            };

            var ds = _dba.GetDataSet("[dbo].[GetEmployeePayslipData]", parameters);
            if (ds == null || ds.Tables.Count < 2 || ds.Tables[0].Rows.Count == 0)
                return null;

            var hRow = ds.Tables[0].Rows[0];
            var model = new PayslipReportModel
            {
                PayrollRecordId = Convert.ToInt64(hRow["PayrollRecordID"]),
                PayrollPeriodId = Convert.ToInt32(hRow["PayrollPeriodID"]),
                PeriodCode = hRow["PeriodCode"]?.ToString() ?? string.Empty,
                PeriodName = hRow["PeriodName"]?.ToString() ?? string.Empty,
                PayrollYear = Convert.ToInt32(hRow["PayrollYear"]),
                PayrollMonth = Convert.ToInt32(hRow["PayrollMonth"]),
                StartDate = Convert.ToDateTime(hRow["StartDate"]),
                EndDate = Convert.ToDateTime(hRow["EndDate"]),
                PaymentDate = hRow["PaymentDate"] != DBNull.Value ? Convert.ToDateTime(hRow["PaymentDate"]) : null,

                EmployeeId = Convert.ToInt32(hRow["EmployeeID"]),
                EmployeeNumber = hRow["EmployeeNumber"]?.ToString() ?? string.Empty,
                EmployeeName = hRow["EmployeeName"]?.ToString() ?? string.Empty,
                NIC = hRow["NIC"] != DBNull.Value ? hRow["NIC"]?.ToString() : null,
                Email = hRow["Email"] != DBNull.Value ? hRow["Email"]?.ToString() : null,
                DepartmentId = hRow["DepartmentID"] != DBNull.Value ? Convert.ToInt32(hRow["DepartmentID"]) : null,
                DepartmentName = hRow["DepartmentName"]?.ToString() ?? "Unassigned",
                DesignationId = hRow["DesignationID"] != DBNull.Value ? Convert.ToInt32(hRow["DesignationID"]) : null,
                DesignationName = hRow["DesignationName"]?.ToString() ?? "Staff",

                BankName = hRow["BankName"] != DBNull.Value ? hRow["BankName"]?.ToString() : null,
                BankAccountNumber = hRow["BankAccountNumber"] != DBNull.Value ? hRow["BankAccountNumber"]?.ToString() : null,
                BankBranch = hRow["BankBranch"] != DBNull.Value ? hRow["BankBranch"]?.ToString() : null,

                BasicSalary = Convert.ToDecimal(hRow["BasicSalary"]),
                ScheduledWorkingDays = Convert.ToDecimal(hRow["ScheduledWorkingDays"]),
                WorkedDays = Convert.ToDecimal(hRow["WorkedDays"]),
                PaidLeaveDays = Convert.ToDecimal(hRow["PaidLeaveDays"]),
                UnpaidLeaveDays = Convert.ToDecimal(hRow["UnpaidLeaveDays"]),
                AbsentDays = Convert.ToDecimal(hRow["AbsentDays"]),
                OvertimeMinutes = Convert.ToInt32(hRow["OvertimeMinutes"]),
                OvertimeAmount = Convert.ToDecimal(hRow["OvertimeAmount"]),

                TotalEarnings = Convert.ToDecimal(hRow["TotalEarnings"]),
                AllowanceTotal = Convert.ToDecimal(hRow["AllowanceTotal"]),
                DeductionTotal = Convert.ToDecimal(hRow["DeductionTotal"]),
                EmployeeContributionTotal = Convert.ToDecimal(hRow["EmployeeContributionTotal"]),
                EmployerContributionTotal = Convert.ToDecimal(hRow["EmployerContributionTotal"]),
                GrossSalary = Convert.ToDecimal(hRow["GrossSalary"]),
                TaxableEarnings = Convert.ToDecimal(hRow["TaxableEarnings"]),
                PensionableEarnings = Convert.ToDecimal(hRow["PensionableEarnings"]),
                NetSalary = Convert.ToDecimal(hRow["NetSalary"]),
                EmployerPayrollCost = Convert.ToDecimal(hRow["EmployerPayrollCost"]),

                PayrollStatus = hRow["PayrollStatus"]?.ToString() ?? string.Empty,
                ValidationStatus = hRow["ValidationStatus"]?.ToString() ?? string.Empty,
                PayslipNumber = hRow["PayslipNumber"]?.ToString() ?? string.Empty,
                IsFinalized = hRow["IsFinalized"] != DBNull.Value && Convert.ToBoolean(hRow["IsFinalized"]),
                FinalizedDate = hRow["FinalizedDate"] != DBNull.Value ? Convert.ToDateTime(hRow["FinalizedDate"]) : null,
                FinalizedBy = hRow["FinalizedBy"] != DBNull.Value ? hRow["FinalizedBy"]?.ToString() : null,
                ProcessedDate = hRow["ProcessedDate"] != DBNull.Value ? Convert.ToDateTime(hRow["ProcessedDate"]) : null,
                ProcessedBy = hRow["ProcessedBy"] != DBNull.Value ? hRow["ProcessedBy"]?.ToString() : null,

                CompanyName = hRow["CompanyName"]?.ToString() ?? string.Empty,
                CompanyAddress = hRow["CompanyAddress"]?.ToString() ?? string.Empty,
                CompanyPhone = hRow["CompanyPhone"]?.ToString() ?? string.Empty,
                CompanyEmail = hRow["CompanyEmail"]?.ToString() ?? string.Empty,
                CompanyRegistrationNumber = hRow["CompanyRegistrationNumber"]?.ToString() ?? string.Empty
            };

            // Items (Table 1)
            var itemsTable = ds.Tables[1];
            foreach (DataRow iRow in itemsTable.Rows)
            {
                model.Items.Add(new PayslipItemModel
                {
                    PayrollItemId = Convert.ToInt64(iRow["PayrollItemID"]),
                    PayrollRecordId = Convert.ToInt64(iRow["PayrollRecordID"]),
                    SalaryComponentId = iRow["SalaryComponentID"] != DBNull.Value ? Convert.ToInt32(iRow["SalaryComponentID"]) : null,
                    ComponentCode = iRow["ComponentCode"]?.ToString() ?? string.Empty,
                    ComponentName = iRow["ComponentName"]?.ToString() ?? string.Empty,
                    ComponentType = iRow["ComponentType"]?.ToString() ?? string.Empty,
                    CalculationType = iRow["CalculationType"]?.ToString() ?? string.Empty,
                    PercentageBase = iRow["PercentageBase"] != DBNull.Value ? iRow["PercentageBase"]?.ToString() : null,
                    ConfiguredValue = Convert.ToDecimal(iRow["ConfiguredValue"]),
                    CalculationBaseAmount = Convert.ToDecimal(iRow["CalculationBaseAmount"]),
                    CalculatedAmount = Convert.ToDecimal(iRow["CalculatedAmount"]),
                    CalculationOrder = Convert.ToInt32(iRow["CalculationOrder"]),
                    Taxable = iRow["Taxable"] != DBNull.Value && Convert.ToBoolean(iRow["Taxable"]),
                    Pensionable = iRow["Pensionable"] != DBNull.Value && Convert.ToBoolean(iRow["Pensionable"]),
                    GrossAffecting = iRow["GrossAffecting"] != DBNull.Value && Convert.ToBoolean(iRow["GrossAffecting"]),
                    NetAffecting = iRow["NetAffecting"] != DBNull.Value && Convert.ToBoolean(iRow["NetAffecting"]),
                    EmployerContribution = iRow["EmployerContribution"] != DBNull.Value && Convert.ToBoolean(iRow["EmployerContribution"]),
                    Remarks = iRow["Remarks"] != DBNull.Value ? iRow["Remarks"]?.ToString() : null
                });
            }

            return model;
        });
    }

    // Returns the result produced by get employee payslip history.
    public async Task<PagedPayslipResult<PayslipHistoryItemDTO>> GetEmployeePayslipHistoryAsync(
        int employeeId, int? year, int pageNumber, int pageSize)
    {
        return await Task.Run(() =>
        {
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId },
                new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)year ?? DBNull.Value },
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = pageSize }
            };

            var dt = _dba.GetData("[dbo].[GetEmployeePayslipHistory]", parameters);
            var result = new PagedPayslipResult<PayslipHistoryItemDTO>
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalCount = 0
            };

            if (dt == null || dt.Rows.Count == 0)
                return result;

            result.TotalCount = Convert.ToInt32(dt.Rows[0]["TotalRecords"]);

            foreach (DataRow row in dt.Rows)
            {
                result.Items.Add(new PayslipHistoryItemDTO
                {
                    PayrollRecordId = Convert.ToInt64(row["PayrollRecordID"]),
                    PayrollPeriodId = Convert.ToInt32(row["PayrollPeriodID"]),
                    PeriodCode = row["PeriodCode"]?.ToString() ?? string.Empty,
                    PeriodName = row["PeriodName"]?.ToString() ?? string.Empty,
                    PayrollYear = Convert.ToInt32(row["PayrollYear"]),
                    PayrollMonth = Convert.ToInt32(row["PayrollMonth"]),
                    StartDate = Convert.ToDateTime(row["StartDate"]),
                    EndDate = Convert.ToDateTime(row["EndDate"]),
                    PaymentDate = row["PaymentDate"] != DBNull.Value ? Convert.ToDateTime(row["PaymentDate"]) : null,
                    EmployeeId = Convert.ToInt32(row["EmployeeID"]),
                    EmployeeNumber = row["EmployeeNumber"]?.ToString() ?? string.Empty,
                    EmployeeName = row["EmployeeName"]?.ToString() ?? string.Empty,
                    DepartmentName = row["DepartmentName"]?.ToString() ?? "Unassigned",
                    DesignationName = row["DesignationName"]?.ToString() ?? "Staff",
                    BasicSalary = Convert.ToDecimal(row["BasicSalary"]),
                    TotalEarnings = Convert.ToDecimal(row["TotalEarnings"]),
                    AllowanceTotal = Convert.ToDecimal(row["AllowanceTotal"]),
                    DeductionTotal = Convert.ToDecimal(row["DeductionTotal"]),
                    GrossSalary = Convert.ToDecimal(row["GrossSalary"]),
                    NetSalary = Convert.ToDecimal(row["NetSalary"]),
                    ScheduledWorkingDays = Convert.ToDecimal(row["ScheduledWorkingDays"]),
                    WorkedDays = Convert.ToDecimal(row["WorkedDays"]),
                    PaidLeaveDays = Convert.ToDecimal(row["PaidLeaveDays"]),
                    UnpaidLeaveDays = Convert.ToDecimal(row["UnpaidLeaveDays"]),
                    OvertimeMinutes = Convert.ToInt32(row["OvertimeMinutes"]),
                    OvertimeAmount = Convert.ToDecimal(row["OvertimeAmount"]),
                    PayrollStatus = row["PayrollStatus"]?.ToString() ?? string.Empty,
                    IsFinalized = row["IsFinalized"] != DBNull.Value && Convert.ToBoolean(row["IsFinalized"]),
                    FinalizedDate = row["FinalizedDate"] != DBNull.Value ? Convert.ToDateTime(row["FinalizedDate"]) : null,
                    PayslipNumber = row["PayslipNumber"]?.ToString() ?? string.Empty
                });
            }

            return result;
        });
    }

    // Returns the result produced by get payroll period payslip employees.
    public async Task<PagedPayslipResult<PayslipEmployeeListItemDTO>> GetPayrollPeriodPayslipEmployeesAsync(
        int payrollPeriodId, int? departmentId, int? employeeId, string? searchTerm, int pageNumber, int pageSize)
    {
        return await Task.Run(() =>
        {
            var parameters = new[]
            {
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = payrollPeriodId },
                new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)employeeId ?? DBNull.Value },
                new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)searchTerm ?? DBNull.Value },
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = pageSize }
            };

            var dt = _dba.GetData("[dbo].[GetPayrollPeriodPayslipEmployees]", parameters);
            var result = new PagedPayslipResult<PayslipEmployeeListItemDTO>
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalCount = 0
            };

            if (dt == null || dt.Rows.Count == 0)
                return result;

            result.TotalCount = Convert.ToInt32(dt.Rows[0]["TotalRecords"]);

            foreach (DataRow row in dt.Rows)
            {
                result.Items.Add(new PayslipEmployeeListItemDTO
                {
                    PayrollRecordId = Convert.ToInt64(row["PayrollRecordID"]),
                    PayrollPeriodId = Convert.ToInt32(row["PayrollPeriodID"]),
                    PeriodCode = row["PeriodCode"]?.ToString() ?? string.Empty,
                    PeriodName = row["PeriodName"]?.ToString() ?? string.Empty,
                    PayrollYear = Convert.ToInt32(row["PayrollYear"]),
                    PayrollMonth = Convert.ToInt32(row["PayrollMonth"]),
                    StartDate = Convert.ToDateTime(row["StartDate"]),
                    EndDate = Convert.ToDateTime(row["EndDate"]),
                    PaymentDate = row["PaymentDate"] != DBNull.Value ? Convert.ToDateTime(row["PaymentDate"]) : null,
                    EmployeeId = Convert.ToInt32(row["EmployeeID"]),
                    EmployeeNumber = row["EmployeeNumber"]?.ToString() ?? string.Empty,
                    EmployeeName = row["EmployeeName"]?.ToString() ?? string.Empty,
                    DepartmentId = row["DepartmentID"] != DBNull.Value ? Convert.ToInt32(row["DepartmentID"]) : null,
                    DepartmentName = row["DepartmentName"]?.ToString() ?? "Unassigned",
                    DesignationId = row["DesignationID"] != DBNull.Value ? Convert.ToInt32(row["DesignationID"]) : null,
                    DesignationName = row["DesignationName"]?.ToString() ?? "Staff",
                    BasicSalary = Convert.ToDecimal(row["BasicSalary"]),
                    TotalEarnings = Convert.ToDecimal(row["TotalEarnings"]),
                    AllowanceTotal = Convert.ToDecimal(row["AllowanceTotal"]),
                    DeductionTotal = Convert.ToDecimal(row["DeductionTotal"]),
                    GrossSalary = Convert.ToDecimal(row["GrossSalary"]),
                    NetSalary = Convert.ToDecimal(row["NetSalary"]),
                    EmployerPayrollCost = Convert.ToDecimal(row["EmployerPayrollCost"]),
                    ScheduledWorkingDays = Convert.ToDecimal(row["ScheduledWorkingDays"]),
                    WorkedDays = Convert.ToDecimal(row["WorkedDays"]),
                    OvertimeMinutes = Convert.ToInt32(row["OvertimeMinutes"]),
                    OvertimeAmount = Convert.ToDecimal(row["OvertimeAmount"]),
                    PayrollStatus = row["PayrollStatus"]?.ToString() ?? string.Empty,
                    ValidationStatus = row["ValidationStatus"]?.ToString() ?? string.Empty,
                    IsFinalized = row["IsFinalized"] != DBNull.Value && Convert.ToBoolean(row["IsFinalized"]),
                    FinalizedDate = row["FinalizedDate"] != DBNull.Value ? Convert.ToDateTime(row["FinalizedDate"]) : null,
                    FinalizedBy = row["FinalizedBy"] != DBNull.Value ? row["FinalizedBy"]?.ToString() : null,
                    PayslipNumber = row["PayslipNumber"]?.ToString() ?? string.Empty
                });
            }

            return result;
        });
    }

    // Returns the result produced by get payroll register report.
    public async Task<PayrollRegisterReportModel?> GetPayrollRegisterReportAsync(
        int payrollPeriodId, int? departmentId, int? employeeId, string requestedBy)
    {
        if (string.IsNullOrWhiteSpace(requestedBy))
            throw new ArgumentException("Authenticated user identity is required for payroll register export.", nameof(requestedBy));

        return await Task.Run(() =>
        {
            var parameters = new[]
            {
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = payrollPeriodId },
                new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)employeeId ?? DBNull.Value },
                new SqlParameter("@RequestedBy", SqlDbType.NVarChar, 100) { Value = requestedBy.Trim() }
            };

            var ds = _dba.GetDataSet("[dbo].[GetPayrollRegisterReport]", parameters);
            if (ds == null || ds.Tables.Count < 2 || ds.Tables[0].Rows.Count == 0)
                return null;

            var mRow = ds.Tables[0].Rows[0];
            var model = new PayrollRegisterReportModel
            {
                Metadata = new PayrollRegisterMetadata
                {
                    PayrollPeriodId = Convert.ToInt32(mRow["PayrollPeriodID"]),
                    PeriodCode = mRow["PeriodCode"]?.ToString() ?? string.Empty,
                    PeriodName = mRow["PeriodName"]?.ToString() ?? string.Empty,
                    PayrollYear = Convert.ToInt32(mRow["PayrollYear"]),
                    PayrollMonth = Convert.ToInt32(mRow["PayrollMonth"]),
                    StartDate = Convert.ToDateTime(mRow["StartDate"]),
                    EndDate = Convert.ToDateTime(mRow["EndDate"]),
                    PaymentDate = mRow["PaymentDate"] != DBNull.Value ? Convert.ToDateTime(mRow["PaymentDate"]) : null,
                    PeriodStatus = mRow["PeriodStatus"]?.ToString() ?? string.Empty,
                    CompanyName = mRow["CompanyName"]?.ToString() ?? string.Empty,
                    CompanyAddress = mRow["CompanyAddress"]?.ToString() ?? string.Empty,
                    TotalRecordCount = Convert.ToInt32(mRow["TotalRecordCount"]),
                    TotalBasicSalary = Convert.ToDecimal(mRow["TotalBasicSalary"]),
                    TotalAllowances = Convert.ToDecimal(mRow["TotalAllowances"]),
                    TotalGrossSalary = Convert.ToDecimal(mRow["TotalGrossSalary"]),
                    TotalEmployeeContributions = Convert.ToDecimal(mRow["TotalEmployeeContributions"]),
                    TotalDeductions = Convert.ToDecimal(mRow["TotalDeductions"]),
                    TotalNetSalary = Convert.ToDecimal(mRow["TotalNetSalary"]),
                    TotalEmployerContributions = Convert.ToDecimal(mRow["TotalEmployerContributions"]),
                    TotalEmployerPayrollCost = Convert.ToDecimal(mRow["TotalEmployerPayrollCost"]),
                    GeneratedDate = Convert.ToDateTime(mRow["GeneratedDate"]),
                    GeneratedBy = mRow["GeneratedBy"]?.ToString() ?? requestedBy.Trim()
                }
            };

            var rowsTable = ds.Tables[1];
            foreach (DataRow row in rowsTable.Rows)
            {
                model.Rows.Add(new PayrollRegisterRow
                {
                    PayrollRecordId = Convert.ToInt64(row["PayrollRecordID"]),
                    PayrollPeriodId = Convert.ToInt32(row["PayrollPeriodID"]),
                    EmployeeId = Convert.ToInt32(row["EmployeeID"]),
                    EmployeeNumber = row["EmployeeNumber"]?.ToString() ?? string.Empty,
                    EmployeeName = row["EmployeeName"]?.ToString() ?? string.Empty,
                    NIC = row["NIC"] != DBNull.Value ? row["NIC"]?.ToString() : null,
                    DepartmentName = row["DepartmentName"]?.ToString() ?? "Unassigned",
                    DesignationName = row["DesignationName"]?.ToString() ?? "Staff",
                    BankName = row["BankName"] != DBNull.Value ? row["BankName"]?.ToString() : null,
                    BankAccountNumber = row["BankAccountNumber"] != DBNull.Value ? row["BankAccountNumber"]?.ToString() : null,
                    BankBranch = row["BankBranch"] != DBNull.Value ? row["BankBranch"]?.ToString() : null,
                    ScheduledWorkingDays = Convert.ToDecimal(row["ScheduledWorkingDays"]),
                    WorkedDays = Convert.ToDecimal(row["WorkedDays"]),
                    PaidLeaveDays = Convert.ToDecimal(row["PaidLeaveDays"]),
                    UnpaidLeaveDays = Convert.ToDecimal(row["UnpaidLeaveDays"]),
                    AbsentDays = Convert.ToDecimal(row["AbsentDays"]),
                    OvertimeMinutes = Convert.ToInt32(row["OvertimeMinutes"]),
                    OvertimeAmount = Convert.ToDecimal(row["OvertimeAmount"]),
                    BasicSalary = Convert.ToDecimal(row["BasicSalary"]),
                    AllowanceTotal = Convert.ToDecimal(row["AllowanceTotal"]),
                    GrossSalary = Convert.ToDecimal(row["GrossSalary"]),
                    EmployeeContributionTotal = Convert.ToDecimal(row["EmployeeContributionTotal"]),
                    DeductionTotal = Convert.ToDecimal(row["DeductionTotal"]),
                    NetSalary = Convert.ToDecimal(row["NetSalary"]),
                    EmployerContributionTotal = Convert.ToDecimal(row["EmployerContributionTotal"]),
                    EmployerPayrollCost = Convert.ToDecimal(row["EmployerPayrollCost"]),
                    PayslipNumber = row["PayslipNumber"]?.ToString() ?? string.Empty,
                    IsFinalized = row["IsFinalized"] != DBNull.Value && Convert.ToBoolean(row["IsFinalized"]),
                    FinalizedDate = row["FinalizedDate"] != DBNull.Value ? Convert.ToDateTime(row["FinalizedDate"]) : null,
                    FinalizedBy = row["FinalizedBy"] != DBNull.Value ? row["FinalizedBy"]?.ToString() : null
                });
            }

            return model;
        });
    }

    // Converts data through resolve employee id into the expected format.
    public int? ResolveEmployeeId(string loginId)
    {
        try
        {
            var query = @"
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

            var dt = _dba.GetDataByQuery(query, new[] { new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = loginId } });
            if (dt != null && dt.Rows.Count > 0 && dt.Rows[0]["EmployeeID"] != DBNull.Value)
            {
                return Convert.ToInt32(dt.Rows[0]["EmployeeID"]);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to resolve EmployeeID for LoginID {LoginID}", loginId);
        }
        return null;
    }

    // Returns the result produced by get record employee id.
    public async Task<int?> GetRecordEmployeeIdAsync(long payrollRecordId)
    {
        return await Task.Run(() =>
        {
            try
            {
                var query = @"SELECT [EmployeeID] FROM [dbo].[GP_PayrollRecords] WHERE [PayrollRecordID] = @PayrollRecordID;";
                var dt = _dba.GetDataByQuery(query, new[] { new SqlParameter("@PayrollRecordID", SqlDbType.BigInt) { Value = payrollRecordId } });
                if (dt != null && dt.Rows.Count > 0 && dt.Rows[0]["EmployeeID"] != DBNull.Value)
                {
                    return Convert.ToInt32(dt.Rows[0]["EmployeeID"]);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get EmployeeID for PayrollRecordID {RecordID}", payrollRecordId);
            }
            return (int?)null;
        });
    }
}

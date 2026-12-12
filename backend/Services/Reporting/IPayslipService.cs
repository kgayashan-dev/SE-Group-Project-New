using backend.Model;
using backend.Reports.Models;

namespace backend.Services.Reporting;

// Provides the payslip business operations used by the application.
public interface IPayslipService
{
    Task<PayslipReportModel?> GetPayslipDataAsync(long payrollRecordId, string requestedBy);

    Task<PagedPayslipResult<PayslipHistoryItemDTO>> GetEmployeePayslipHistoryAsync(
        int employeeId, int? year, int pageNumber, int pageSize);

    Task<PagedPayslipResult<PayslipEmployeeListItemDTO>> GetPayrollPeriodPayslipEmployeesAsync(
        int payrollPeriodId, int? departmentId, int? employeeId, string? searchTerm, int pageNumber, int pageSize);

    Task<PayrollRegisterReportModel?> GetPayrollRegisterReportAsync(
        int payrollPeriodId, int? departmentId, int? employeeId, string requestedBy);

    int? ResolveEmployeeId(string loginId);

    Task<int?> GetRecordEmployeeIdAsync(long payrollRecordId);
}

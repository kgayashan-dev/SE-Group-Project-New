using backend.Reports.Models;

namespace backend.Services.Reporting;

// Provides the excel report business operations used by the application.
public interface IExcelReportService
{
    byte[] GeneratePayrollRegisterExcel(PayrollRegisterReportModel model);
}

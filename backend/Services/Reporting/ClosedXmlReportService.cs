using backend.Reports.Excel;
using backend.Reports.Models;
using Microsoft.Extensions.Logging;

namespace backend.Services.Reporting;

// Provides the closed xml report business operations used by the application.
public class ClosedXmlReportService : IExcelReportService
{
    private readonly ILogger<ClosedXmlReportService> _logger;

    public ClosedXmlReportService(ILogger<ClosedXmlReportService> logger)
    {
        _logger = logger;
    }

    // Builds the output for generate payroll register excel from the supplied data.
    public byte[] GeneratePayrollRegisterExcel(PayrollRegisterReportModel model)
    {
        if (model == null)
            throw new ArgumentNullException(nameof(model));

        _logger.LogInformation("Generating Payroll Register Excel workbook for Period {PeriodCode} with {Count} records",
            model.Metadata.PeriodCode, model.Rows.Count);

        var workbook = new PayrollRegisterWorkbook(model);
        return workbook.Generate();
    }
}

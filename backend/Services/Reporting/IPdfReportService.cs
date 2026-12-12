using backend.Reports.Models;

namespace backend.Services.Reporting;

// Provides the pdf report business operations used by the application.
public interface IPdfReportService
{
    byte[] GeneratePayslipPdf(PayslipReportModel model);

    byte[] GenerateBulkPayslipsZip(IEnumerable<PayslipReportModel> models, string periodCode);
}

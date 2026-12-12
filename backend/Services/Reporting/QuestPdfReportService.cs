using System.IO.Compression;
using backend.HelperClasses;
using backend.Reports.Models;
using backend.Reports.Pdf;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;

namespace backend.Services.Reporting;

// Provides the quest pdf report business operations used by the application.
public class QuestPdfReportService : IPdfReportService
{
    private readonly ILogger<QuestPdfReportService> _logger;

    public QuestPdfReportService(ILogger<QuestPdfReportService> logger)
    {
        _logger = logger;
    }

    // Builds the output for generate payslip pdf from the supplied data.
    public byte[] GeneratePayslipPdf(PayslipReportModel model)
    {
        if (model == null)
            throw new ArgumentNullException(nameof(model));

        if (!model.ValidateReconciliation(out var reconciliationError))
        {
            _logger.LogError("Payslip generation rejected due to reconciliation failure: {Error}", reconciliationError);
            throw new InvalidOperationException($"Payslip financial reconciliation failed: {reconciliationError}");
        }

        var document = new EmployeePayslipDocument(model);
        return document.GeneratePdf();
    }

    // Builds the output for generate bulk payslips zip from the supplied data.
    public byte[] GenerateBulkPayslipsZip(IEnumerable<PayslipReportModel> models, string periodCode)
    {
        if (models == null)
            throw new ArgumentNullException(nameof(models));

        using var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            var usedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var model in models)
            {
                if (!model.ValidateReconciliation(out var recError))
                {
                    _logger.LogError("Bulk payslips export aborted. Reconciliation failed for employee {EmployeeNumber}: {Error}",
                        model.EmployeeNumber, recError);
                    throw new InvalidOperationException(
                        $"Bulk payslips export aborted. Financial reconciliation failed for employee {model.EmployeeNumber} ({model.EmployeeName}): {recError}");
                }

                var baseFileName = FileNameSanitizer.Sanitize($"Payslip_{periodCode}_{model.EmployeeNumber}.pdf", "payslip.pdf");
                var fileName = baseFileName;
                int suffix = 1;
                while (usedFileNames.Contains(fileName))
                {
                    var nameWithoutExt = Path.GetFileNameWithoutExtension(baseFileName);
                    var ext = Path.GetExtension(baseFileName);
                    fileName = $"{nameWithoutExt}_{suffix++}{ext}";
                }
                usedFileNames.Add(fileName);

                var entry = archive.CreateEntry(fileName, CompressionLevel.Optimal);
                using var entryStream = entry.Open();
                var pdfBytes = GeneratePayslipPdf(model);
                entryStream.Write(pdfBytes, 0, pdfBytes.Length);
            }
        }

        return memoryStream.ToArray();
    }
}

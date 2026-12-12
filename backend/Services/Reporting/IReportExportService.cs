using backend.Model;

namespace backend.Services.Reporting;

// Provides the report export business operations used by the application.
public interface IReportExportService
{
    Task<ReportExportResultDTO> ExportAsync(ReportExportRequestDTO request, string userId, string? ipAddress, string? userAgent);
    Task<List<ReportExportHistoryItemDTO>> GetExportHistoryAsync(string userId, int limit = 50);
}
